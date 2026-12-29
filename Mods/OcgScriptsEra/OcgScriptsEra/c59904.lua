--御神体 (Sacred Phallus)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local COUNTER_FAITH=COUNTER_FAITH or 0x1e0c
local ERA_FLAG_PHA_SLAVE=ERA_FLAG_PHA_SLAVE or 0xe0fa
function s.initial_effect(c)
	c:EnableCounterPermit(COUNTER_FAITH,LOCATION_SZONE)
	--Cannot be Special Summoned normally from Extra Deck
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(aux.FALSE)
	c:RegisterEffect(e0)
	--① Continuous in S/T Zone: cannot direct attack, EX SS lock to Phallicism, untargetable
	local e1a=Effect.CreateEffect(c)
	e1a:SetType(EFFECT_TYPE_FIELD)
	e1a:SetCode(EFFECT_CANNOT_DIRECT_ATTACK)
	e1a:SetRange(LOCATION_SZONE)
	e1a:SetTargetRange(LOCATION_MZONE,0)
	c:RegisterEffect(e1a)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_FIELD)
	e1b:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1b:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1b:SetRange(LOCATION_SZONE)
	e1b:SetTargetRange(1,0)
	e1b:SetTarget(function(_,tc) return tc:IsLocation(LOCATION_EXTRA) and not tc:IsSetCard(SET_PHALLICISM) end)
	c:RegisterEffect(e1b)
	local e1c=Effect.CreateEffect(c)
	e1c:SetType(EFFECT_TYPE_SINGLE)
	e1c:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1c:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e1c:SetRange(LOCATION_SZONE)
	e1c:SetValue(aux.tgoval)
	c:RegisterEffect(e1c)
	--② Quick Effect in S/T Zone (HOPT): remove 1 Faith Counter; place 1 opp MZone/GY monster in S/T Zone as Phallicism Slave
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_SZONE)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCountLimit(1,id)
	e2:SetCost(s.slcost)
	e2:SetTarget(s.sltg)
	e2:SetOperation(s.slop)
	c:RegisterEffect(e2)
	--③ Continuous: when a Phallicism S/T (except Sacred Phallus) is activated, place 1 Faith Counter (max 20 via this effect)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_CHAINING)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCondition(s.ctcon)
	e3:SetOperation(s.ctop)
	c:RegisterEffect(e3)
	--④ End Phase: slaves serve (+1 counter each), own EP burn 100*counters, and if 4+ slaves transform into 159904
	local e4=Effect.CreateEffect(c)
	e4:SetCategory(CATEGORY_COUNTER+CATEGORY_DAMAGE+CATEGORY_SPECIAL_SUMMON)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(s.epop)
	c:RegisterEffect(e4)
end
function s.slcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsCanRemoveCounter(tp,COUNTER_FAITH,1,REASON_COST) end
	c:RemoveCounter(tp,COUNTER_FAITH,1,REASON_COST)
end
function s.slfilter(c)
	return c:IsType(TYPE_MONSTER) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and not c:IsForbidden()
end
function s.sltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
		and Duel.IsExistingMatchingCard(s.slfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil) end
end
function s.slop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOFIELD)
	local tc=Duel.SelectMatchingCard(tp,s.slfilter,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil):GetFirst()
	if tc and Duel.MoveToField(tc,tp,tp,LOCATION_SZONE,POS_FACEUP,true) then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetCode(EFFECT_CHANGE_TYPE)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
		e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
		tc:RegisterEffect(e1)
		tc:RegisterFlagEffect(ERA_FLAG_PHA_SLAVE,RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET,0,1)
		Era.Trigger(e:GetHandler(),"enslave",tc,0,e:GetHandler(),tp)
	end
end
function s.ctcon(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	return re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and rc:IsSetCard(SET_PHALLICISM)
		and not rc:IsCode(59904,159904) and e:GetHandler():GetCounter(COUNTER_FAITH)<20
end
function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	e:GetHandler():AddCounter(COUNTER_FAITH,1)
end
function s.slavefilter(c)
	return c:IsFaceup() and c:GetFlagEffect(ERA_FLAG_PHA_SLAVE)>0
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local slaves=Duel.GetMatchingGroup(s.slavefilter,tp,LOCATION_SZONE,0,nil)
	if #slaves>0 then
		for tc in aux.Next(slaves) do
			if Era.IsMale(tc) and not Era.IsFemale(tc) then
				Era.Trigger(c,"ep_service_male",tc,0,c,tp)
			elseif Era.IsFemale(tc) then
				Era.Trigger(c,"ep_service",tc,0,c,tp)
			end
			c:AddCounter(COUNTER_FAITH,1)
		end
	end
	if Duel.GetTurnPlayer()==tp then
		local ct=c:GetCounter(COUNTER_FAITH)
		if ct>0 then
			Duel.Damage(1-tp,ct*100,REASON_EFFECT)
			Era.Trigger(c,"ep_damage",nil,ct,c,tp)
		end
		if Duel.GetMatchingGroupCount(s.slavefilter,tp,LOCATION_ONFIELD,0,nil)>=4
			and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			Era.Trigger(c,"awaken",nil,0,c,tp)
			if Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)>0 then
				local tk=Duel.CreateToken(tp,159904)
				if Duel.SpecialSummon(tk,0,tp,tp,true,false,POS_FACEUP)>0 then
					--Prevent 159904 from firing a second End Phase trigger in the same End Phase it just awakened
					tk:RegisterFlagEffect(159904,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END,0,1)
				end
			end
		end
	end
end
