--惑乱魔アティプス / Wakuranma Atypus
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,3,s.lcheck)
	--① Marked with Atypus cannot be destroyed by battle; 0 ATK or 4+ marks negated
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_INDESTRUCTIBLE_BATTLE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(0,LOCATION_MZONE)
	e1:SetTarget(s.indtg)
	e1:SetValue(1)
	c:RegisterEffect(e1)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_FIELD)
	e1b:SetCode(EFFECT_DISABLE)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetTargetRange(0,LOCATION_MZONE)
	e1b:SetTarget(s.distg)
	c:RegisterEffect(e1b)
	--② Gains 200 ATK per total opponent marks; direct attack if all opponent monsters are marked
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_SINGLE)
	e2b:SetCode(EFFECT_DIRECT_ATTACK)
	e2b:SetCondition(s.dircon)
	c:RegisterEffect(e2b)
	--③ Quick: target opponent monster; stamp bit 12 and set ATK/DEF to 0
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,0))
	e3:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_DEFCHANGE)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id)
	e3:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e3:SetTarget(s.webtg)
	e3:SetOperation(s.webop)
	c:RegisterEffect(e3)
	--④ When battling opponent monster: equip it and gain 200 * marks ATK
	local e4=Effect.CreateEffect(c)
	e4:SetDescription(aux.Stringid(id,1))
	e4:SetCategory(CATEGORY_EQUIP+CATEGORY_ATKCHANGE)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e4:SetCode(EVENT_BATTLE_START)
	e4:SetCountLimit(1,id+100)
	e4:SetCondition(s.eqcon)
	e4:SetTarget(s.eqtg)
	e4:SetOperation(s.eqop)
	c:RegisterEffect(e4)
	--⑤ Attack announce: lethal direct attack win + ally Wakuranma attack narration
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_ATTACK_ANNOUNCE)
	e5:SetRange(LOCATION_MZONE)
	e5:SetOperation(s.atkop)
	c:RegisterEffect(e5)
	--⑥ End Phase reactions
	local e6=Effect.CreateEffect(c)
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_MZONE)
	e6:SetCountLimit(1)
	e6:SetOperation(s.reacop)
	c:RegisterEffect(e6)
end
function s.mfilter(c)
	return c:IsSetCard(0x108a) or c:IsSetCard(SET_WAKURANMA)
end
function s.lcheck(g,lc,sumtype,tp)
	return g:IsExists(s.mfilter,1,nil)
end
function s.indtg(e,c)
	return c:IsFaceup() and Era.Wakuranma.HasBit(c,12)
end
function s.distg(e,c)
	return c:IsFaceup() and (c:GetAttack()==0 or Era.Wakuranma.Count(c)>=4)
end
function s.atkval(e,c)
	local g=Duel.GetMatchingGroup(Card.IsFaceup,c:GetControler(),0,LOCATION_MZONE,nil)
	local total=0
	for tc in aux.Next(g) do total=total+Era.Wakuranma.Count(tc) end
	return total*200
end
function s.dircon(e)
	local g=Duel.GetMatchingGroup(Card.IsFaceup,e:GetHandlerPlayer(),0,LOCATION_MZONE,nil)
	if #g==0 then return true end
	return not g:IsExists(function(tc) return Era.Wakuranma.Count(tc)==0 end,1,nil)
end
function s.webtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsFaceup() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.webop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	Era.Wakuranma.AddBit(tc,12)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_SET_ATTACK_FINAL)
	e1:SetValue(0)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	tc:RegisterEffect(e1)
	local e2=e1:Clone()
	e2:SetCode(EFFECT_SET_DEFENSE_FINAL)
	tc:RegisterEffect(e2)
	if Era.Gender(tc)==ERA_GENDER_FEMALE then
		Era.Trigger(c,"web_lingerie_f",tc,0,c,tp)
	elseif Era.HasPenis(tc) then
		Era.Trigger(c,"web_lingerie_m",tc,0,c,tp)
	end
end
function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	local bc=e:GetHandler():GetBattleTarget()
	return bc and bc:IsControler(1-tp)
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler():GetBattleTarget(),1,0,0)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() or not bc or not bc:IsRelateToBattle() then return end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local cnt=Era.Wakuranma.Count(bc)
	if Era.Gender(bc)==ERA_GENDER_FEMALE then
		Era.Trigger(c,"web_capture_f",bc,0,c,tp)
	elseif Era.HasPenis(bc) then
		Era.Trigger(c,"web_capture_m",bc,0,c,tp)
	end
	if cnt>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(cnt*200)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(e1)
	end
	if Duel.Equip(tp,bc,c,true) then
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_EQUIP_LIMIT)
		e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD)
		e2:SetValue(function(e,tc) return tc==c end)
		bc:RegisterEffect(e2)
	end
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local a=Duel.GetAttacker()
	if not a or a:GetControler()~=tp or not a:IsSetCard(SET_WAKURANMA) then return end
	local d=Duel.GetAttackTarget()
	if a==c then
		if d==nil then
			local atk=c:GetAttack()
			local lp=Duel.GetLP(1-tp)
			if atk>=lp then
				Era.Trigger(c,"direct_capture",nil,1,c,tp)
				Duel.Win(tp,0x10)
			else
				local low=(lp-atk)<=3000 and 1 or 0
				Era.Trigger(c,"direct_harass",nil,low,c,tp)
			end
		end
	elseif d and d:IsFaceup() then
		if Era.Gender(d)==ERA_GENDER_FEMALE then
			Era.Trigger(c,"ally_attack_f",d,0,a,tp)
		elseif Era.HasPenis(d) then
			Era.Trigger(c,"ally_attack_m",d,0,a,tp)
		end
	end
end
function s.reacop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local og=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(og) do
		if Era.IsGendered(tc) then
			if Era.Wakuranma.HasBit(tc,12) then
				Era.Trigger(c,"ep_lingerie",tc,0,c,tp)
			end
			local cnt=Era.Wakuranma.Count(tc)
			local atk=tc:GetAttack()
			local batk=tc:GetBaseAttack()
			if cnt>=4 or atk==0 then
				local mode=(cnt>=4 and atk==0) and 3 or cnt>=4 and 2 or batk==0 and 1 or 0
				Era.Trigger(c,"ep_bound",tc,mode,c,tp)
			end
		end
	end
	local eq=c:GetEquipGroup():Filter(Card.IsType,nil,TYPE_MONSTER)
	for tc in aux.Next(eq) do
		if Era.Gender(tc)==ERA_GENDER_FEMALE then
			Era.Trigger(c,"ep_equipped_f",tc,0,c,tp)
		elseif Era.HasPenis(tc) then
			Era.Trigger(c,"ep_equipped_m",tc,0,c,tp)
		end
	end
end
