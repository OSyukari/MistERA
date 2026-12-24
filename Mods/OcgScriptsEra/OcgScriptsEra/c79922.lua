-- 79922 Cow-Print Bikini.alc (牛柄ビキニ.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local SET_HOLSTEIN=SET_HOLSTEIN or 0xe46
local AROUSE_CHANCE_FLAG=id+300000
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	-- Activate: equip to 1 face-up female monster
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_EQUIP)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_CONTINUOUS_TARGET)
	e0:SetTarget(s.eqtg)
	e0:SetOperation(s.eqop)
	c:RegisterEffect(e0)
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_EQUIP_LIMIT)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	limit:SetValue(function(_,tc) return s.female(tc) end)
	c:RegisterEffect(limit)
	-- ① Equipped monster's effects are negated, and it must attack if able
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_EQUIP)
	e1:SetCode(EFFECT_DISABLE)
	c:RegisterEffect(e1)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_EQUIP)
	e1b:SetCode(EFFECT_MUST_ATTACK)
	c:RegisterEffect(e1b)
	-- ② Start of Battle Phase: make 1 face-up monster on the field Aroused (50% + 10% per E.R.A S/T chance to negate its attack)
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_PHASE+PHASE_BATTLE_START)
	e2:SetRange(LOCATION_SZONE)
	e2:SetCountLimit(1)
	e2:SetTarget(s.artg)
	e2:SetOperation(s.arop)
	c:RegisterEffect(e2)
	-- ③ If a monster's attack is negated: draw 1 card and gain 1000 LP
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_DRAW+CATEGORY_RECOVER)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_DELAY)
	e3:SetCode(EVENT_ATTACK_DISABLED)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTarget(s.drtg)
	e3:SetOperation(s.drop)
	c:RegisterEffect(e3)
end

function s.female(c)
	return c:IsFaceup() and Era.IsFemale(c)
end

function s.affinity(c)
	return c:IsFaceup() and (c:IsSetCard(SET_DOT_ALC) or c:IsSetCard(SET_HOLSTEIN))
end

function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and s.female(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.female,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,s.female,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end

function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c,tc=e:GetHandler(),Duel.GetFirstTarget()
	if c:IsRelateToEffect(e) and tc and tc:IsRelateToEffect(e) and s.female(tc) and Duel.Equip(tp,c,tc) then
		if s.affinity(tc) then
			Era.Trigger(c,"equip_affinity",tc,50)
		else
			Era.Trigger(c,"equip",tc,150)
		end
	end
end

function s.erastfilter(c)
	return c:IsFaceup() and isEra(c)
end

function s.artg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
end

function s.arop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	local cnt=Duel.GetMatchingGroupCount(s.erastfilter,tp,LOCATION_SZONE,0,nil)
	local chance=math.min(100,50+cnt*10)
	Era.SetAroused(tc,c,RESET_EVENT+RESETS_STANDARD,true)
	tc:ResetFlagEffect(AROUSE_CHANCE_FLAG)
	tc:RegisterFlagEffect(AROUSE_CHANCE_FLAG,RESET_EVENT+RESETS_STANDARD,0,1,chance)
	if tc:GetFlagEffect(AROUSE_CHANCE_FLAG+1)==0 then
		tc:RegisterFlagEffect(AROUSE_CHANCE_FLAG+1,RESET_EVENT+RESETS_STANDARD,0,1)
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
		e1:SetCode(EVENT_ATTACK_ANNOUNCE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetCondition(s.negatkcon)
		e1:SetOperation(s.negatkop)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1,true)
	end
	Era.Trigger(c,"arouse",tc,150)
end

function s.negatkcon(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetHandler()
	return Era.IsAroused(tc) and tc:GetFlagEffect(AROUSE_CHANCE_FLAG)>0
end

function s.negatkop(e,tp,eg,ep,ev,re,r,rp)
	local tc=e:GetHandler()
	local chance=tc:GetFlagEffectLabel(AROUSE_CHANCE_FLAG) or 50
	if chance>=100 or math.random(100)<=chance then
		Duel.NegateAttack()
	end
end

function s.drtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,1) end
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,1000)
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end

function s.drop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	Duel.Recover(tp,1000,REASON_EFFECT)
	Duel.Draw(tp,1,REASON_EFFECT)
	local ec=c:GetEquipTarget()
	if ec and ec:IsFaceup() then
		Era.Trigger(c,"milk",ec,150)
	end
end
