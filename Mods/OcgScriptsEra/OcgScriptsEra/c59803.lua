--59803 トリップアロマリリス－ジャスミン (Trip Aromalilith Jasmine)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,aux.FilterBoolFunction(Card.IsType,TYPE_EFFECT),2,3,s.lcheck)
	--① Quick Main Phase (HOPT): SS 1 TripAroma (except self) from GY, then +1 Aphrodisiac Counter & arouse 1 opp monster; Plant SS lock
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function() return Duel.IsMainPhase() end)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Continuous: opp monsters with Aphrodisiac Counters cannot declare attacks, cannot activate effects, and have effects negated
	local e2a=Effect.CreateEffect(c)
	e2a:SetType(EFFECT_TYPE_FIELD)
	e2a:SetCode(EFFECT_CANNOT_ATTACK_ANNOUNCE)
	e2a:SetRange(LOCATION_MZONE)
	e2a:SetTargetRange(0,LOCATION_MZONE)
	e2a:SetTarget(function(e,tc) return tc:GetCounter(COUNTER_APHRODISIAC)>0 end)
	c:RegisterEffect(e2a)
	local e2b=e2a:Clone()
	e2b:SetCode(EFFECT_CANNOT_TRIGGER)
	c:RegisterEffect(e2b)
	local e2c=e2a:Clone()
	e2c:SetCode(EFFECT_DISABLE)
	c:RegisterEffect(e2c)
	--Reaction narration (silent End Phase continuous for JP リアクション効果)
	local e3r=Effect.CreateEffect(c)
	e3r:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3r:SetCode(EVENT_PHASE+PHASE_END)
	e3r:SetRange(LOCATION_MZONE)
	e3r:SetCountLimit(1)
	e3r:SetOperation(s.reactop)
	c:RegisterEffect(e3r)
	--Attack & post-attack binding narration
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_ATTACK_ANNOUNCE)
	e4:SetOperation(s.atkop)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e5:SetCode(EVENT_BATTLED)
	e5:SetCondition(function(e) return Duel.GetAttacker()==e:GetHandler() end)
	e5:SetOperation(function(e,tp) Era.Trigger(e:GetHandler(),"attack_direct",nil,1,e:GetHandler(),tp) end)
	c:RegisterEffect(e5)
end

function s.lcheck(g,lc,sumtype,tp)
	return g:IsExists(Card.IsSetCard,1,nil,SET_TRIP_AROMA)
end

function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_TRIP_AROMA) and not c:IsCode(id) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.spfilter),tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
		if #g>0 and Duel.SpecialSummon(g,0,tp,tp,false,false,POS_FACEUP)>0 then
			local og=Duel.GetMatchingGroup(Card.IsFaceup,tp,0,LOCATION_MZONE,nil)
			if #og>0 then
				Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
				local tc=og:Select(tp,1,1,nil):GetFirst()
				if tc then
					Era.Trigger(c,"arouse",tc,1,c,tp)
					Era.SetAroused(tc,c,nil,false,c)
					Era.AddAphrodisiacCounter(tc,c,1,c)
				end
			end
		end
	end
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(function(_,sc) return not sc:IsRace(RACE_PLANT) end)
	e1:SetReset(RESET_PHASE+PHASE_END)
	Duel.RegisterEffect(e1,tp)
end

function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsFaceup() then return end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_APHRODISIAC)>0 end,tp,0,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		Era.Trigger(c,"react",tc,tc:GetCounter(COUNTER_APHRODISIAC),c,tp)
	end
end

function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=Duel.GetAttackTarget()
	if bc then
		Era.Trigger(c,"attack_monster",bc,1,c,tp)
	else
		Era.Trigger(c,"attack_direct",nil,1,c,tp)
	end
end
