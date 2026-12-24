--惑乱魔クラリア / Wakuranma Cularia
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,2,s.lcheck)
	Era.Wakuranma.RegisterBattleTracker()
	--① Link Summon: revive opponent monster with 4 random marks & negated, then recover/SS own Wakuranma
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.lcon)
	e1:SetTarget(s.ltg)
	e1:SetOperation(s.lop)
	c:RegisterEffect(e1)
	--② Opponent turn Quick: target opponent monster; +1 attack & stamp bit 14
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100)
	e2:SetHintTiming(0,TIMING_BATTLE_START)
	e2:SetCondition(s.atkcon)
	e2:SetTarget(s.atktg)
	e2:SetOperation(s.atkop)
	c:RegisterEffect(e2)
	--③ Attacked: target opponent monster; if 4+ marks, battle indest + gain its ATK + stamp bit 14
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetCategory(CATEGORY_ATKCHANGE)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e3:SetCode(EVENT_BE_BATTLE_TARGET)
	e3:SetCountLimit(1,id+200)
	e3:SetCondition(s.btcon)
	e3:SetTarget(s.bttg)
	e3:SetOperation(s.btop)
	c:RegisterEffect(e3)
	--④ Damage Step End mandatory: if no Wakuranma left field, stamp 1 random mark on attacker
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_DAMAGE_STEP_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCondition(s.dscon)
	e4:SetOperation(s.dsop)
	c:RegisterEffect(e4)
end
function s.mfilter(c)
	return c:IsSetCard(0x108a) or c:IsSetCard(SET_WAKURANMA)
end
function s.lcheck(g,lc,sumtype,tp)
	return g:IsExists(s.mfilter,1,nil)
end
function s.lcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK)
end
function s.oppfilter(c,e,tp)
	return c:IsType(TYPE_MONSTER) and c:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp)
end
function s.ltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.oppfilter,tp,0,LOCATION_GRAVE+LOCATION_REMOVED,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,1-tp,LOCATION_GRAVE+LOCATION_REMOVED)
end
function s.gyfilter(c,e,tp,canSp)
	return c:IsSetCard(SET_WAKURANMA) and c:IsType(TYPE_MONSTER)
		and (c:IsAbleToHand() or (canSp and c:IsCanBeSpecialSummoned(e,0,tp,false,false)))
end
function s.lop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.oppfilter),tp,0,LOCATION_GRAVE+LOCATION_REMOVED,1,1,nil,e,tp):GetFirst()
	if not tc then return end
	if Duel.SpecialSummonStep(tc,0,tp,1-tp,false,false,POS_FACEUP_ATTACK) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
		local e2=e1:Clone()
		e2:SetCode(EFFECT_DISABLE_EFFECT)
		tc:RegisterEffect(e2)
	end
	Duel.SpecialSummonComplete()
	if tc:IsLocation(LOCATION_MZONE) and tc:IsFaceup() then
		Era.Wakuranma.AddRandom(tc,4)
		local canSp=Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		local g=Duel.GetMatchingGroup(aux.NecroValleyFilter(s.gyfilter),tp,LOCATION_GRAVE,0,nil,e,tp,canSp)
		if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
			local sc=g:Select(tp,1,1,nil):GetFirst()
			if sc then
				local b1=sc:IsAbleToHand()
				local b2=canSp and sc:IsCanBeSpecialSummoned(e,0,tp,false,false)
				local op=0
				if b1 and b2 then op=Duel.SelectOption(tp,aux.Stringid(id,4),aux.Stringid(id,5))
				elseif b2 then op=1 end
				if op==0 then Duel.SendtoHand(sc,nil,REASON_EFFECT) Duel.ConfirmCards(1-tp,sc)
				else Duel.SpecialSummon(sc,0,tp,tp,false,false,POS_FACEUP) end
			end
		end
		if Era.IsGendered(tc) then Era.Trigger(e:GetHandler(),"drag_back",tc,0,e:GetHandler(),tp) end
	end
end
function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()~=tp
end
function s.atktg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsFaceup() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EXTRA_ATTACK)
		e1:SetValue(1)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e1)
		Era.Wakuranma.AddBit(tc,14)
	end
end
function s.btcon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	return a and a:IsControler(1-tp) and Duel.GetAttackTarget()==e:GetHandler()
end
function s.bttg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsFaceup() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.btop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	local a=Duel.GetAttacker()
	if not tc or not tc:IsRelateToEffect(e) or not tc:IsFaceup() then return end
	local cnt=Era.Wakuranma.Count(tc)
	local same=(a==tc)
	if cnt>=4 then
		if c:IsRelateToEffect(e) and c:IsFaceup() then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_INDESTRUCTIBLE_BATTLE)
			e1:SetValue(1)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
			c:RegisterEffect(e1)
			local boost=math.max(0,tc:GetAttack())
			if boost>0 then
				local e2=Effect.CreateEffect(c)
				e2:SetType(EFFECT_TYPE_SINGLE)
				e2:SetCode(EFFECT_UPDATE_ATTACK)
				e2:SetValue(boost)
				e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
				c:RegisterEffect(e2)
			end
		end
		Era.Wakuranma.AddBit(tc,14)
		if not same and a and a:IsRelateToBattle() and a:IsFaceup() then
			Era.Wakuranma.AddBit(a,14)
		end
	end
	local mode=(same and cnt>=4) and 3 or (same and 2) or (cnt>=4 and 1) or 0
	if Era.IsGendered(tc) then
		Era.Trigger(c,"counter_command",tc,mode,c,tp)
	end
	if not same and cnt>=4 and a and a:IsFaceup() and Era.IsGendered(a) then
		Era.Trigger(c,"counter_command_atk",a,0,c,tp)
	end
end
function s.dscon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	return a and a:IsControler(1-tp) and a:IsRelateToBattle() and a:IsFaceup()
		and not Era.Wakuranma.LeftFieldThisBattle(tp)
end
function s.dsop(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	if a and a:IsFaceup() then
		Era.Wakuranma.AddRandom(a,1)
	end
end
