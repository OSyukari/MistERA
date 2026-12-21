-- Negustar Winda
local s,id=GetID()
local N=Era.Negustar
local places=LOCATION_DECK+LOCATION_GRAVE
function s.initial_effect(c)
	N.xyz(c,2,39551,TYPE_SPELL,EVENT_SPSUMMON_SUCCESS)
	N.ignition(c,0,s.valid,s.set,false,s.cost)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	return N.pay(e,tp,chk==0,true,Duel.GetLocationCount(tp,LOCATION_SZONE)<=0)
end
function s.filter(tc)
	return tc:IsCode(79604,99550) and tc:IsSSetable()
end
function s.valid(e,tp)
	return Duel.IsExistingMatchingCard(s.filter,tp,places,0,1,nil)
end
function s.set(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.filter),tp,places,0,1,1,nil):GetFirst()
	if not tc or Duel.SSet(tp,tc)==0 then return end
	local permission=Effect.CreateEffect(e:GetHandler())
	permission:SetType(EFFECT_TYPE_SINGLE)
	permission:SetProperty(EFFECT_FLAG_SET_AVAILABLE)
	permission:SetCode(tc:IsType(TYPE_TRAP) and EFFECT_TRAP_ACT_IN_SET_TURN or EFFECT_QP_ACT_IN_SET_TURN)
	permission:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
	tc:RegisterEffect(permission)
end
