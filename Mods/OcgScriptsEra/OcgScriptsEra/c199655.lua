--拉比林斯肉穴 (Labrynth Onahole) — Generated Normal Trap for 99655
function c199655.initial_effect(c)
	--① Target 1 face-up opp monster: shift gender, drain ATK by stored monster's original DEF, destroy & burn if 0
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(199655,0))
	e1:SetCategory(CATEGORY_ATKCHANGE+CATEGORY_DESTROY+CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_DAMAGE_STEP)
	e1:SetHintTiming(TIMING_DAMAGE_STEP,TIMINGS_CHECK_MONSTER+TIMING_DAMAGE_STEP+TIMING_END_PHASE)
	e1:SetTarget(c199655.target)
	e1:SetOperation(c199655.activate)
	c:RegisterEffect(e1)
	--Vanish cleanly when leaving the Spell & Trap Zone so the generated Trap does not pollute GY/Deck
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EVENT_LEAVE_FIELD)
	e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e2:SetOperation(c199655.vanishop)
	c:RegisterEffect(e2)
end
function c199655.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsFaceup() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local g=Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_ATKCHANGE,g,1,0,0)
end
function c199655.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if not (tc and tc:IsRelateToEffect(e) and tc:IsFaceup()) then return end
	if Era.IsFemale(tc) then
		Era.SetGender(tc,c,ERA_GENDER_FUTANARI)
	elseif Era.Gender(tc)==ERA_GENDER_NONE then
		Era.SetGender(tc,c,ERA_GENDER_MALE)
	end
	local defVal=c:GetFlagEffect(199655)>0 and c:GetFlagEffectLabel(199655) or 0
	Era.NotifyCards(tp,tc,{c})
	Stage.Notify("duel:99655:drain",tp,Era.OriginCode(tc),0,1,Era.OriginOwner(c),Era.OriginCode(c))
	if defVal>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(-defVal)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e1)
	end
	if tc:GetAttack()==0 then
		local origAtk=math.max(0,tc:GetBaseAttack())
		if Duel.Destroy(tc,REASON_EFFECT)>0 and origAtk>0 then
			Duel.Damage(1-tp,origAtk,REASON_EFFECT)
		end
	end
end
function c199655.vanishop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsLocation(LOCATION_ONFIELD) then
		Duel.SendtoDeck(c,nil,-2,REASON_RULE)
	end
end
