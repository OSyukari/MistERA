--39802 トリップアロマージ－マジョラム (Trip Aromage Marjoram)
local s,id=GetID()
function s.initial_effect(c)
	--① Hand Ignition (HOPT): if you control another Plant, SS self + 1 Lv1 TripAroma from Deck, then +1 Aphrodisiac Counter & arouse 1 opp monster; Plant SS lock
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② GY Ignition (HOPT): pay 800 LP; place self face-up in opp S/T Zone if no Marjoram there
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.plcon)
	e2:SetCost(s.plcost)
	e2:SetTarget(s.pltg)
	e2:SetOperation(s.plop)
	c:RegisterEffect(e2)
	--③ Continuous in S/T Zone: controller's monsters with Aphrodisiac Counters lose 1 Level/Rank/Link (min 1)
	local e3a=Effect.CreateEffect(c)
	e3a:SetType(EFFECT_TYPE_FIELD)
	e3a:SetCode(EFFECT_UPDATE_LEVEL)
	e3a:SetRange(LOCATION_SZONE)
	e3a:SetTargetRange(LOCATION_MZONE,0)
	e3a:SetTarget(function(e,tc) return tc:GetCounter(COUNTER_APHRODISIAC)>0 and tc:IsLevelAbove(2) end)
	e3a:SetValue(-1)
	c:RegisterEffect(e3a)
	local e3b=e3a:Clone()
	e3b:SetCode(EFFECT_UPDATE_RANK)
	e3b:SetTarget(function(e,tc) return tc:GetCounter(COUNTER_APHRODISIAC)>0 and tc:IsRankAbove(2) end)
	c:RegisterEffect(e3b)
	local e3c=Effect.CreateEffect(c)
	e3c:SetType(EFFECT_TYPE_FIELD)
	e3c:SetCode(EFFECT_CHANGE_LINK)
	e3c:SetRange(LOCATION_SZONE)
	e3c:SetTargetRange(LOCATION_MZONE,0)
	e3c:SetTarget(function(e,tc) return tc:GetCounter(COUNTER_APHRODISIAC)>0 and tc:IsType(TYPE_LINK) and tc:GetOriginalLink()>1 end)
	e3c:SetValue(function(e,tc) return math.max(1,tc:GetOriginalLink()-1) end)
	c:RegisterEffect(e3c)
	--Reaction narration (silent End Phase continuous for JP リアクション効果)
	local e3r=Effect.CreateEffect(c)
	e3r:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3r:SetCode(EVENT_PHASE+PHASE_END)
	e3r:SetRange(LOCATION_SZONE)
	e3r:SetCountLimit(1)
	e3r:SetOperation(s.reactop)
	c:RegisterEffect(e3r)
end

function s.cfilter(c)
	return c:IsFaceup() and c:IsRace(RACE_PLANT) and not c:IsCode(id)
end
function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.spfilter(c,e,tp)
	return c:IsSetCard(SET_TRIP_AROMA) and c:IsLevel(1) and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>=2
		and not Duel.IsPlayerAffectedByEffect(tp,CARD_BLUEEYES_SPIRIT)
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
		and Duel.IsExistingMatchingCard(s.spfilter,tp,LOCATION_DECK,0,1,nil,e,tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,2,tp,LOCATION_HAND+LOCATION_DECK)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>=2
		and not Duel.IsPlayerAffectedByEffect(tp,CARD_BLUEEYES_SPIRIT)
		and Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)>0 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
		local g=Duel.SelectMatchingCard(tp,s.spfilter,tp,LOCATION_DECK,0,1,1,nil,e,tp)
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

function s.plcon(e,tp,eg,ep,ev,re,r,rp)
	return not Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(id) end,tp,0,LOCATION_SZONE,1,nil)
end
function s.plcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,800) end
	Duel.PayLPCost(tp,800)
end
function s.pltg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 end
end
function s.plop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 then
		Era.Trigger(c,"bloom",nil,1,c,tp)
		if Duel.MoveToField(c,tp,1-tp,LOCATION_SZONE,POS_FACEUP,true) then
			local e1=Effect.CreateEffect(c)
			e1:SetCode(EFFECT_CHANGE_TYPE)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD-RESET_TURN_SET)
			e1:SetValue(TYPE_SPELL+TYPE_CONTINUOUS)
			c:RegisterEffect(e1)
		end
	end
end

function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsFaceup() then return end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:GetCounter(COUNTER_APHRODISIAC)>0 end,tp,LOCATION_MZONE,0,nil)
	for tc in aux.Next(g) do
		Era.Trigger(c,"react",tc,tc:GetCounter(COUNTER_APHRODISIAC),c,tp)
	end
end
