--ファリシズム・イスク (Phallicism Isk)
local s,id=GetID()
local SET_PHALLICISM=SET_PHALLICISM or 0xe7a
local COUNTER_FAITH=COUNTER_FAITH or 0x1e0c
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,s.matfilter,1,1)
	--① On Link Summon: opponent SS 1 Female monster from hand with effects negated
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_LINK) end)
	e1:SetOperation(s.lpop)
	c:RegisterEffect(e1)
	--② GY ignition: if you control Sacred Phallus, SS self
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100)
	e2:SetCondition(s.fortcon)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--③ Quick Effect: if you control Sacred Phallus, send self to GY; opponent chooses banish 2 random opp EX OR deep kiss + 100 dmg + 1 Faith Counter
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_REMOVE+CATEGORY_DAMAGE+CATEGORY_COUNTER)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e3:SetCountLimit(1,id+200)
	e3:SetCondition(s.fortcon)
	e3:SetCost(s.svcost)
	e3:SetOperation(s.svop)
	c:RegisterEffect(e3)
end
function s.matfilter(c) return c:IsSetCard(SET_PHALLICISM) and not c:IsType(TYPE_LINK) end
function s.fortfilter(c) return c:IsFaceup() and c:IsCode(59904,159904) end
function s.fortsz(c) return c:IsFaceup() and c:IsCode(59904) end
function s.awakenfilter(c) return c:IsFaceup() and c:IsCode(159904) end
function s.fortcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.fortfilter,tp,LOCATION_ONFIELD,0,1,nil)
end
function s.oppspfilter(c,e,opp)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and c:IsCanBeSpecialSummoned(e,0,opp,false,false)
end
function s.lpop(e,tp,eg,ep,ev,re,r,rp)
	local opp=1-tp
	if Duel.GetLocationCount(opp,LOCATION_MZONE)<=0 then return end
	local g=Duel.GetMatchingGroup(s.oppspfilter,opp,LOCATION_HAND,0,nil,e,opp)
	if #g==0 then return end
	Duel.Hint(HINT_SELECTMSG,opp,HINTMSG_SPSUMMON)
	local tc=g:Select(opp,1,1,nil):GetFirst()
	if tc and Duel.SpecialSummonStep(tc,0,opp,opp,false,false,POS_FACEUP) then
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
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
end
function s.svcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToGraveAsCost() end
	Duel.SendtoGrave(c,REASON_COST)
end
function s.calc_tier(tp)
	local ct=0
	local g=Duel.GetMatchingGroup(s.fortsz,tp,LOCATION_SZONE,0,nil)
	for tc in aux.Next(g) do ct=ct+tc:GetCounter(COUNTER_FAITH) end
	ct=ct+1
	if Duel.IsExistingMatchingCard(s.awakenfilter,tp,LOCATION_MZONE,0,1,nil) then ct=ct+20 end
	if Duel.GetFlagEffect(tp,79911)>0 then ct=ct+10 end
	if Duel.GetFlagEffect(tp,99320)>0 then ct=ct*2 end
	if ct>=20 then return 5 elseif ct>=10 then return 4 elseif ct>=5 then return 3 elseif ct>=2 then return 2 else return 1 end
end
function s.svop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local awakened=Duel.IsExistingMatchingCard(s.awakenfilter,tp,LOCATION_MZONE,0,1,nil)
	local branch
	if awakened then
		branch=3
	else
		local op=Duel.SelectOption(1-tp,aux.Stringid(id,0),aux.Stringid(id,1))
		branch=(op==0) and 1 or 0
	end
	local tier=s.calc_tier(tp)
	Era.Trigger(c,"service",nil,tier*10+branch,c,tp)
	if branch==1 or branch==3 then
		local exg=Duel.GetMatchingGroup(Card.IsAbleToRemove,tp,0,LOCATION_EXTRA,nil)
		if #exg>0 then
			local rg=exg:RandomSelect(tp,math.min(2,#exg))
			Duel.Remove(rg,POS_FACEUP,REASON_EFFECT)
		end
	end
	if branch==0 or branch==3 then
		Duel.Damage(1-tp,100,REASON_EFFECT)
		local fg=Duel.GetMatchingGroup(s.fortsz,tp,LOCATION_SZONE,0,nil)
		if #fg>0 then
			local fc=#fg==1 and fg:GetFirst() or fg:Select(tp,1,1,nil):GetFirst()
			if fc then fc:AddCounter(COUNTER_FAITH,1) end
		end
	end
end
