-- Climax Magic Cannon (99630)
-- JP 99630_絶頂魔導キャノン.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	-- Can activate from hand while Climax Magic Laboratory is on your field
	local eh=Effect.CreateEffect(c)
	eh:SetType(EFFECT_TYPE_SINGLE)
	eh:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	eh:SetCondition(function(e) return Era.ClimaxMagic.HasLab(e:GetHandlerPlayer()) end)
	c:RegisterEffect(eh)
	-- ①: Choose 1 of 2 options (activate only 1 per turn)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.ct3filter(c,tp)
	return c:IsFaceup() and c:IsCanRemoveCounter(tp,0x1,3,REASON_EFFECT)
end
function s.cmctfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_CLIMAX_MAGIC) and c:GetCounter(0x1)>0
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=Duel.IsExistingMatchingCard(s.ct3filter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp)
		and Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_ONFIELD,1,nil)
	local b2=Duel.IsExistingMatchingCard(s.cmctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil)
	if chk==0 then return b1 or b2 end
	local ops,vals={},{}
	if b1 then ops[#ops+1]=aux.Stringid(id,0); vals[#vals+1]=1 end
	if b2 then ops[#ops+1]=aux.Stringid(id,1); vals[#vals+1]=2 end
	local sel=vals[Duel.SelectOption(tp,table.unpack(ops))+1]
	e:SetLabel(sel)
	if sel==1 then
		e:SetCategory(CATEGORY_DESTROY+CATEGORY_TOGRAVE)
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,1-tp,LOCATION_ONFIELD)
	else
		e:SetCategory(CATEGORY_DAMAGE)
		Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,200)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local sel=e:GetLabel()
	local c=e:GetHandler()
	if sel==1 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
		local cc=Duel.SelectMatchingCard(tp,s.ct3filter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil,tp):GetFirst()
		if not cc or not cc:RemoveCounter(tp,0x1,3,REASON_EFFECT) then return end
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
		local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_ONFIELD,1,1,nil):GetFirst()
		if not tc then return end
		if tc:IsType(TYPE_MONSTER) and Era.IsGendered(tc) then
			Era.Trigger(c,"ray_monster",tc,1,nil,tp)
			Duel.SendtoGrave(tc,REASON_RULE)
		else
			Duel.Destroy(tc,REASON_EFFECT)
		end
	else
		local g=Duel.GetMatchingGroup(s.cmctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,nil)
		local total=0
		for tc in aux.Next(g) do
			local n=tc:GetCounter(0x1)
			if n>0 and tc:RemoveCounter(tp,0x1,n,REASON_EFFECT) then
				total=total+n
			end
		end
		if total>0 then
			Era.Trigger(c,"ray_duelist",nil,total,nil,tp)
			Duel.Damage(1-tp,total*200,REASON_EFFECT)
		end
	end
end
