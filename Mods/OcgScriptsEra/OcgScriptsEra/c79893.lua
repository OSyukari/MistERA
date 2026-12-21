--ィークギア・プリズンキャッスル (MadMachine Prison Castle)
function c79893.initial_effect(c)
	local attack=Effect.CreateEffect(c)
	attack:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	attack:SetRange(LOCATION_SZONE)
	attack:SetCode(EVENT_ATTACK_ANNOUNCE)
	attack:SetOperation(function(e,tp)
		local a=Duel.GetAttacker()
		if a and a:IsControler(1-tp) then Era.Trigger(e:GetHandler(),"attack",a,0,e:GetHandler()) end
	end)
	c:RegisterEffect(attack)
	c:EnableCounterPermit(COUNTER_MADMACHINE_CASTLE,LOCATION_SZONE)
	c:EnableCounterPermit(COUNTER_APHRODISIAC,LOCATION_ONFIELD)
	--① Activate (HOPT): optionally banish 1 Female from your field or either GY -> place Castle Counters = its Level
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE+CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,79893+EFFECT_COUNT_CODE_OATH)
	e1:SetOperation(c79893.actop)
	c:RegisterEffect(e1)
	--② If your MadMachine monster would be destroyed by battle/effect, remove 1 Castle Counter instead
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2:SetCode(EFFECT_DESTROY_REPLACE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTarget(c79893.reptg)
	e2:SetValue(c79893.repval)
	e2:SetOperation(c79893.repop)
	c:RegisterEffect(e2)
	--③ While this card has >=8 Castle Counters, when your MadMachine battles, opp cannot activate effects until end of Damage Step
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e3:SetCode(EFFECT_CANNOT_ACTIVATE)
	e3:SetRange(LOCATION_SZONE)
	e3:SetTargetRange(0,1)
	e3:SetCondition(c79893.actcon)
	e3:SetValue(1)
	c:RegisterEffect(e3)
	--④ Mandatory: when you Normal/Special Summon a Lv>=8 MadMachine, arouse all gendered monsters on field (MadMachines can attack), +1 Aphrodisiac Counter each, +1 Castle Counter here
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_COUNTER)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_SUMMON_SUCCESS)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCondition(c79893.sprcon)
	e4:SetOperation(c79893.sprop)
	c:RegisterEffect(e4)
	local e4b=e4:Clone()
	e4b:SetCode(EVENT_SPSUMMON_SUCCESS)
	c:RegisterEffect(e4b)
end
function c79893.rmfilter(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsAbleToRemove()
		and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
end
function c79893.actop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local g=Duel.GetMatchingGroup(c79893.rmfilter,tp,LOCATION_MZONE+LOCATION_GRAVE,LOCATION_GRAVE,nil)
	if #g>0 and Duel.SelectYesNo(tp,aux.Stringid(79893,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
		local tc=g:Select(tp,1,1,nil):GetFirst()
		if tc then
			local lv=math.max(1,tc:GetLevel())
			if Duel.Remove(tc,POS_FACEUP,REASON_EFFECT)>0 then
				c:AddCounter(COUNTER_MADMACHINE_CASTLE,lv)
				Era.Trigger(c,"castle",tc,c:GetCounter(COUNTER_MADMACHINE_CASTLE),Era.MadMachineDoer(tp,c))
			end
		end
	end
end
function c79893.repfilter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsLocation(LOCATION_MZONE)
		and c:IsSetCard(SET_MAD_MACHINE) and c:IsReason(REASON_BATTLE+REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end
function c79893.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanRemoveCounter(tp,COUNTER_MADMACHINE_CASTLE,1,REASON_EFFECT)
		and eg:IsExists(c79893.repfilter,1,nil,tp) end
	return Duel.SelectEffectYesNo(tp,c,96)
end
function c79893.repval(e,c)
	return c79893.repfilter(c,e:GetHandlerPlayer())
end
function c79893.repop(e,tp,eg,ep,ev,re,r,rp)
	e:GetHandler():RemoveCounter(tp,COUNTER_MADMACHINE_CASTLE,1,REASON_EFFECT)
end
function c79893.actcon(e)
	local c=e:GetHandler()
	if c:GetCounter(COUNTER_MADMACHINE_CASTLE)<8 then return false end
	local tp=e:GetHandlerPlayer()
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	return (a and a:IsControler(tp) and a:IsSetCard(SET_MAD_MACHINE))
		or (d and d:IsControler(tp) and d:IsSetCard(SET_MAD_MACHINE))
end
function c79893.lv8filter(c,tp)
	return c:IsFaceup() and c:IsControler(tp) and c:IsSetCard(SET_MAD_MACHINE) and c:IsLevelAbove(8)
end
function c79893.sprcon(e,tp,eg,ep,ev,re,r,rp)
	return eg:IsExists(c79893.lv8filter,1,nil,tp)
end
function c79893.sprop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local doer=Era.MadMachineDoer(tp,c)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsGendered(tc) end,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		Era.AddAphrodisiacCounter(tc,c,1,doer)
	end
	c:AddCounter(COUNTER_MADMACHINE_CASTLE,1)
	for tc in aux.Next(g) do
		Era.GrantTouch(tc,true)
		Era.SetAroused(tc,c,nil,tc:IsSetCard(SET_MAD_MACHINE),doer)
	end
	if #g>0 then
		Era.Trigger(c,"spread",g,c:GetCounter(COUNTER_MADMACHINE_CASTLE),doer)
	end
end
